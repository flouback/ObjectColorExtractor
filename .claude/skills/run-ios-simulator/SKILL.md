---
name: run-ios-simulator
description: Build ObjectColorExtractor for the iOS simulator, install it fresh, and check extraction end to end. Use when asked to run, test or screenshot the app on iOS, or after UI or model-loading changes.
---

# Run the app in the iOS simulator

1. Open the simulator panel first (iOS simulator tool, action `attach`), so the user can watch.
2. Build. Pick the mode:
   ```bash
   dotnet build -f net11.0-ios -p:Device=                      # download mode (default)
   dotnet build -f net11.0-ios -p:Device= -p:BundleModel=true  # model inside the app
   ```
   Switching modes? Run `dotnet clean -f net11.0-ios` first.
   Bundled mode needs `models/qwen2.5-0.5b-int4/genai_config.json` (see README "Getting the model").
3. For a true first-run test, uninstall first (this deletes the downloaded model in the app):
   ```bash
   xcrun simctl uninstall booted com.companyname.objectcolorextractor
   ```
4. Launch `bin/Debug/net11.0-ios/iossimulator-arm64/ObjectColorExtractor.app` (absolute path).
5. Download mode: the panel should show "qwen2.5-0.5b-int4: 832 MB". Tapping Download takes
   about 13 minutes at the measured speed. Watch progress without screenshots:
   ```bash
   D=$(xcrun simctl get_app_container booted com.companyname.objectcolorextractor data)/Library
   du -sk "$D"/model*; ls "$D/model/genai_config.json"
   ```
6. Test sentences. **Text input lags**: after typing, take a screenshot and confirm the full
   sentence is in the field before tapping Extract. If text doubled, select_all + delete, retype.
   | Sentence | object | color |
   |---|---|---|
   | I want a blue square | square | blue |
   | I want a brown car | car | brown |
   | I want a car | car | |
   | Once upon a time there was a man spoken spanish. | man | |
7. Debug builds log raw model output to `$D/last_outputs.txt` (including the color-check answer).
   Read it when a result looks wrong.
