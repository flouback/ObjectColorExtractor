# AGENTS.md

Guide for coding agents (and people) working on this project. README.md is the user
documentation; this file is the working knowledge: decisions, traps, and how to check work.

## What this is

A .NET MAUI app (Android + iOS) that runs a small language model **on the device** with
ONNX Runtime GenAI. The user types a sentence; the app extracts `object` and `color`.

- "I want a blue square" -> square / blue
- "I want a car" -> car / (empty)
- A missing field stays empty. Never guess.

Hard constraints from the original brief, do not break them:
- .NET MAUI.
- Inference on the device with ONNX Runtime. **No cloud LLM calls** for extraction.
- **Never commit model weights.** `models/`, `*.onnx`, `*.onnx.data`, chunk files and
  `site/` are git-ignored. The README explains how to get the model.

## Dependency

| Dependency | Description  |
|---|---|
| .NET SDK | 11.0.101, MAUI workload 11.0.100 |
| Maui Targets | `net11.0-android;net11.0-ios`  |
| Android | API 37 required by .NET 11; `SupportedOSPlatformVersion` 24 (onnxruntime AAR needs minSdk 24) |
| iOS | Xcode 27.2 required by the .NET 11 iOS pack |
| Runtime | `Microsoft.ML.OnnxRuntimeGenAI` 0.20.0 (pulls OnnxRuntime 1.32.0) |
| iOS extra | `Microsoft.ML.OnnxRuntime.Extensions` 0.14.0 + `-gcc_flags "-lsqlite3 -framework CoreML -lc++ -lz"` |
| Model source | Qwen2.5-0.5B-Instruct int4 ONNX GenAI, 822 MB (third-party conversion: `hazemmabbas/Qwen2.5-0.5B-int4-block-32-acc-3-Instruct-onnx-cpu`) |
| Model download | `https://flouback.com/ai/models/qwen2.5-0.5b-int4/` (`MauiProgram.ModelBaseUrl`) |

## Code map

- `MauiProgram.cs`: DI. Builds `ModelStore`, registers `IIntentExtractor`
  (`OnnxGenAiExtractor`), `ModelDownloader`, `MainPage`. `ModelBaseUrl` lives here.
- `Services/IIntentExtractor.cs`: the seam. Swap runtimes by registering another implementation.
- `Services/ExtractionPrompt.cs`: all prompt text and parsing, runtime-independent.
  - `SystemMessage`: extraction prompt with few-shot examples.
  - `ColorCheckMessage`: second prompt, classifies a word as color/language/size/... .
    **Must stay the second `"""` raw string in the file**: `tools/eval/eval.py` finds the
    prompts by splitting on `"""` (block 1 and block 3).
  - `Parse`: brace-matching JSON extraction, then keeps a field only if all its words appear
    in the sentence.
- `Services/OnnxGenAiExtractor.cs`: greedy decoding, `max_length` 1024, 64 new tokens.
  If a color is proposed, runs the color-check prompt (4 tokens) and drops the color
  unless the answer starts with "color". DEBUG builds append raw output to
  `last_outputs.txt` in the `debugLogDir` passed to the constructor (the app passes `AppDataDirectory`).
- `Services/ModelStore.cs`: where the model folder is. Driven by the `BundleModel` build property.
- `Services/ModelDownloader.cs`: manifest + chunked download, SHA-256 per chunk and per
  file, staging folder `model.download/` renamed to `model/` only when complete, resume.
- MVVM (CommunityToolkit.Mvvm 8.4.0):
  - `ViewModels/MainViewModel.cs`: all page state and actions (`InitializeCommand`,
    `DownloadCommand`, `ExtractCommand`). No MAUI types, so it is unit-tested.
  - `MainPage.xaml`: compiled bindings (`x:DataType="vm:MainViewModel"`). Code-behind only sets
    `BindingContext` and runs `InitializeCommand` in `OnAppearing`. Keep logic out of it.
  - `Services/IModelProvider.cs` + `ModelProvider.cs`: one facade over `ModelStore` and
    `ModelDownloader` (`State` = Ready / NeedsDownload / NeedsUnpack). The view model only sees this.
  - DI in `MauiProgram.cs`: `IModelProvider`, `MainViewModel` and `MainPage` are registered there.
- `tools/publish_model.py`: splits a model folder into 24 MiB chunks + `manifest.json`.
- `tools/eval/`: Mac-side evaluation of the prompts (see "Checking prompt changes").

## Model availability (build-time switch)

- `BundleModel=false` (default): first-run download from `ModelBaseUrl`.
- `BundleModel=true`: model from `BundledModelDir` (default `models/qwen2.5-0.5b-int4`) is
  packed into the app. Defines `BUNDLED_MODEL`.
  - iOS: bundle resources at `<app>/model/`, read in place.
  - Android: uncompressed assets at `assets/model/`, copied to app storage on first run.
- Switching modes in the same folder: `dotnet clean` first, or stale model files stay in the app.
- Play Store base download limit is 200 MB; bundled is for testing/demos/sideloading unless
  moved to Play Asset Delivery.

## Decisions already made (do not reopen without the user)

- **No color word list / dictionary.** The user explicitly rejected it. Non-colors are
  filtered by the second model call (category classification).
- A yes/no "is X a color?" prompt was tried: the 0.5B model says yes to everything. Use the
  category prompt.
- Do not put test words in prompt hints (that leaks the test set into the prompt).
- Greedy decoding only (deterministic).

## Known issues / open work

- Eval: 12/15 sentences, 24/26 words. Failures:
  - gold and silver are classed as "material", so they are dropped.
  - "old wooden chair" -> object "wooden chair" (expected "chair").
  - Two nouns: "A happy child with a yellow kite" -> object "child".
- Decoded text sometimes comes back doubled ("languagelanguage", trailing `"}`). Cause not
  found yet: the C# loop already decodes through a `TokenizerStream`, so look at how the
  stream and `GetSequence` interact in GenAI 0.20. Harmless today because parsing tolerates it.
- Not handled: model version updates, iOS background download.
- Download from the public test site ran at about 1 MB/s (about 13 min for 832 MB).

## Environment traps

- `FileSystem.AppDataDirectory` on iOS is the app's `Library` folder (not `Library/Application Support`).
- iOS `Info.plist` has `NSAllowsLocalNetworking` so a local `http://localhost` model server works.
- iOS simulator text input lags: after typing, take a screenshot and confirm the whole
  sentence is in the field before tapping Extract. Otherwise the app gets "I wa" and returns empty.

## How to check work

CI: `.github/workflows/build.yml` builds Android (ubuntu) and the iOS simulator (macOS) on
every push and pull request, in download mode (no model needed). It also runs the unit tests in `tests/` (`dotnet test tests/ObjectColorExtractor.Tests`).
It does not run the model.

Unit tests: `tests/ObjectColorExtractor.Tests` is a plain net11.0 xUnit project. It compiles the
service files it tests and `ViewModels/MainViewModel.cs` by link (see its csproj), so those
files must not use MAUI APIs (pass platform paths in through constructors). The app csproj
excludes `tests/**`.


1. Build both targets (both modes if you touched model loading):
   ```bash
   dotnet build -f net11.0-ios -p:Device=
   dotnet build -f net11.0-android -p:Device=
   dotnet build -f net11.0-ios -p:Device= -p:BundleModel=true
   ```
2. Prompt or parsing change: run `tools/eval/eval.py` (skill `eval-prompts`). Compare with
   12/15 and do not regress.
3. UI or model-loading change: run in the iOS simulator (skill `run-ios-simulator`) and try
   "I want a blue square", "I want a brown car", "I want a car",
   "Once upon a time there was a man spoken spanish." (expect man / empty).

## Working rules with this user

- Ask before downloads of models or SDKs, accepting licences, publishing, or other
  outward-facing actions.
- Keep the README in step with behaviour changes.
